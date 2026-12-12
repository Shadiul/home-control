using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;

namespace HomeControl.Core;

/// <summary>WiZ (Philips and others) lights and plugs, over the home network. They need nothing from the user.</summary>
/// <param name="targets">Where a search asks. Only tests change this, the port and how long it listens.</param>
public sealed class WizDriver(int port = Wiz.Port, IReadOnlyList<IPAddress>? targets = null, int listenMs = 3000) : IDeviceDriver
{
    public const string DriverId = "wiz";
    public string Id => DriverId;
    public string Name => "WiZ";
    public string Kind => Kinds.Light;
    public string About => "Lights and plugs that use the WiZ app, such as Philips WiZ";
    public string SearchTips =>
        "Check that the light is on and works in the WiZ app, and that \"Allow local communication\" is on in that app's settings. It has to be on the same network as this PC.";
    public bool Unproven => true;

    public async Task<IReadOnlyList<FoundDevice>> FindAsync(IReadOnlyList<DeviceRecord> known, CancellationToken ct = default)
    {
        var ask = (targets ?? HomeNetwork.Broadcasts()).Concat(known.Select(k => IPAddress.TryParse(k.Address, out var a) ? a : null).OfType<IPAddress>());
        var answered = await Wiz.ScanAsync(ask, listenMs, port, ct);
        return (await Task.WhenAll(answered.Select(async d =>
        {
            string module = "";
            try { module = Wiz.Text(await Wiz.CallAsync(d.Key, "getSystemConfig", port: port, ct: ct), "moduleName"); }
            catch (LedException) { } // still listed: pairing asks again
            var what = Wiz.ClassOf(module);
            return new FoundDevice(DriverId, what == WizClass.Socket ? Kinds.Other : Kinds.Light, d.Value, Wiz.Describe(what), d.Key);
        }))).OrderBy(f => HomeNetwork.ToUInt(IPAddress.Parse(f.Address))).ToList();
    }

    /// <summary>There's no pairing. This asks the device what it can do, and saves that.</summary>
    public async Task<DeviceRecord> AddAsync(FoundDevice found, CancellationToken ct = default)
    {
        var system = await Wiz.CallAsync(found.Address, "getSystemConfig", port: port, ct: ct);
        var record = new FoundDevice(found.Driver, found.Kind, found.HardwareId, "", found.Address).ToRecord();
        string module = Wiz.Text(system, "moduleName");
        record.Set("module", module);

        // Newer firmware describes the light in getModelConfig, older in getUserConfig.
        foreach (var method in new[] { "getModelConfig", "getUserConfig" })
        {
            JsonObject model;
            try { model = await Wiz.CallAsync(found.Address, method, port: port, ct: ct); }
            catch (LedException) { continue; }
            if (Wiz.Number(model, "minDimLevel") is { } low and > 0 and < 100) record.Set("min_dimming", low.ToString(CultureInfo.InvariantCulture));
            if ((model["cctRange"] ?? model["extRange"] ?? model["whiteRange"]) is not JsonArray range) continue;
            var kelvin = range.OfType<JsonValue>().Select(v => v.TryGetValue<double>(out var d) ? (int)d : 0).Where(k => k is >= 1000 and <= 10000).ToList();
            if (kelvin.Count < 2) continue;
            record.Set("kelvin_min", kelvin.Min().ToString(CultureInfo.InvariantCulture));
            record.Set("kelvin_max", kelvin.Max().ToString(CultureInfo.InvariantCulture));
            break;
        }
        return record;
    }

    public IDeviceLink Connect(DeviceRecord device) => new WizDevice(device, port, targets);
}

/// <summary>The link to one WiZ device. Each message stands alone (UDP), so there's no connection to keep.</summary>
public sealed class WizDevice : IDeviceLink, IConnectionCheck
{
    const string NoEffect = "none";

    readonly DeviceRecord record;
    readonly int port;
    readonly IReadOnlyList<IPAddress>? targets;
    readonly WizClass what;
    readonly int lowest, kelvinMin, kelvinMax;
    DeviceState? last;

    public event Action<DeviceState>? Reported { add { } remove { } } // it only answers
    public event Action? SettingsChanged;

    public WizDevice(DeviceRecord record, int port = Wiz.Port, IReadOnlyList<IPAddress>? targets = null)
    {
        (this.record, this.port, this.targets) = (record, port, targets);
        what = Wiz.ClassOf(record.Get("module"));
        int Saved(string key, int usual) => int.TryParse(record.Get(key), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : usual;
        lowest = Math.Clamp(Saved("min_dimming", Wiz.LowestDimming), 1, 99);
        (kelvinMin, kelvinMax) = (Saved("kelvin_min", 2700), Saved("kelvin_max", 6500));
        if (kelvinMax <= kelvinMin) (kelvinMin, kelvinMax) = (2700, 6500);
        Features = Build();
    }

    public IReadOnlyList<Feature> Features { get; }
    public string? Missing => null;
    public TimeSpan PollEvery => TimeSpan.FromSeconds(15);
    public bool ReadBack => false;

    List<Feature> Build()
    {
        var f = new List<Feature> { new ToggleFeature(Keys.Power, "Power") };
        if (what == WizClass.Socket) return f;
        if (what == WizClass.Colour) f.Add(new ChoiceFeature(Keys.LightMode, "Light", [new("white", "White"), new("colour", "Colour")]));
        f.Add(new RangeFeature(Keys.Brightness, "Brightness", lowest, 100, Unit: "%"));
        if (what != WizClass.DimmableWhite) f.Add(new RangeFeature(Keys.WhiteTemp, "Warmth", 0, 100));
        if (what == WizClass.Colour) f.Add(new ColourFeature(Keys.Colour, "Colour"));
        var scenes = Wiz.Scenes.Where(s => what == WizClass.Colour || (what == WizClass.TunableWhite ? s.Tunable : s.Dimmable));
        f.Add(new ChoiceFeature(Keys.Effect, "Scene", [new(NoEffect, "None"), .. scenes.Select(s => new Choice(s.Id.ToString(CultureInfo.InvariantCulture), s.Name))])
        {
            Description = "The light's own scenes, from the WiZ app",
        });
        return f;
    }

    // ------------------------------------------------------------ its values and ours

    int ToKelvin(int warmth) => kelvinMin + (int)Math.Round((kelvinMax - kelvinMin) * warmth / 100.0);
    int FromKelvin(int kelvin) => Math.Clamp((int)Math.Round((kelvin - kelvinMin) * 100.0 / (kelvinMax - kelvinMin)), 0, 100);

    /// <summary>
    /// A "getPilot" answer as a state. It only has the values in use, so the others keep what they were.
    /// </summary>
    public DeviceState ToState(JsonObject pilot)
    {
        var d = new Dictionary<string, object> { [Keys.Power] = Wiz.Flag(pilot, "state") };
        if (what == WizClass.Socket) return new DeviceState(d);

        d[Keys.Brightness] = Math.Clamp(Wiz.Number(pilot, "dimming") ?? last?.Int(Keys.Brightness) ?? 100, lowest, 100);
        int scene = Wiz.Number(pilot, "sceneId") ?? 0;
        string effect = scene.ToString(CultureInfo.InvariantCulture);
        bool known = Features.Find<ChoiceFeature>(Keys.Effect)!.Options.Any(o => o.Value == effect);
        d[Keys.Effect] = known ? effect : NoEffect;

        int? kelvin = Wiz.Number(pilot, "temp");
        if (Features.Has(Keys.WhiteTemp)) d[Keys.WhiteTemp] = kelvin is { } k ? FromKelvin(k) : last?.Int(Keys.WhiteTemp) ?? 50;
        if (Features.Has(Keys.Colour))
        {
            var rgb = (R: Wiz.Number(pilot, "r"), G: Wiz.Number(pilot, "g"), B: Wiz.Number(pilot, "b"));
            bool colour = rgb is { R: not null, G: not null, B: not null };
            if (colour)
            {
                var (h, s, _) = ColorMath.RgbToHsv((byte)Math.Clamp(rgb.R!.Value, 0, 255), (byte)Math.Clamp(rgb.G!.Value, 0, 255), (byte)Math.Clamp(rgb.B!.Value, 0, 255));
                d[Keys.Colour] = new HueSat((int)Math.Round(h) % 360, (int)Math.Round(s * 100));
            }
            else d[Keys.Colour] = last?.Colour(Keys.Colour) ?? new HueSat(30, 100);
            d[Keys.LightMode] = colour ? "colour" : kelvin == null && scene > 0 ? "scene" : "white";
        }
        return new DeviceState(d);
    }

    /// <summary>The changes as "setPilot" parameters, and the values the device then has.</summary>
    public (JsonObject Pilot, Dictionary<string, object> Values) ToPilot(IReadOnlyDictionary<string, object> changes)
    {
        var values = new Dictionary<string, object>(changes);
        if (changes.TryGetValue(Keys.Power, out var on) && on is false) return (new JsonObject { ["state"] = false }, new() { [Keys.Power] = false });
        var pilot = new JsonObject { ["state"] = true };
        values[Keys.Power] = true;
        if (what == WizClass.Socket) return (pilot, values);

        if (changes.TryGetValue(Keys.Brightness, out var b) && b is int level) pilot["dimming"] = Math.Clamp(level, lowest, 100);

        if (changes.TryGetValue(Keys.Effect, out var e) && e is string effect && effect != NoEffect && int.TryParse(effect, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            pilot["sceneId"] = id;
            if (Features.Has(Keys.LightMode)) values[Keys.LightMode] = "scene";
            return (pilot, values);
        }

        // Only the brightness: whatever it shows, it keeps showing.
        bool look = changes.Keys.Any(k => k is Keys.LightMode or Keys.WhiteTemp or Keys.Colour or Keys.Effect);
        if (!look) return (pilot, values);
        var now = (last ?? new DeviceState(new Dictionary<string, object>())).With(changes);
        bool colour = Features.Has(Keys.Colour) && (changes.TryGetValue(Keys.LightMode, out var mode) ? mode is "colour" : changes.ContainsKey(Keys.Colour));
        if (colour)
        {
            var c = now.Colour(Keys.Colour) ?? new HueSat(30, 100);
            var (r, g, bl) = ColorMath.HsvToRgb(c.H, c.S / 100.0, 1);
            (pilot["r"], pilot["g"], pilot["b"]) = (r, g, bl);
            values[Keys.Colour] = c;
        }
        else if (Features.Has(Keys.WhiteTemp))
        {
            int warmth = now.Int(Keys.WhiteTemp) ?? 50;
            pilot["temp"] = ToKelvin(warmth);
            values[Keys.WhiteTemp] = warmth;
        }
        if (Features.Has(Keys.LightMode)) values[Keys.LightMode] = colour ? "colour" : "white";
        values[Keys.Effect] = NoEffect;
        return (pilot, values);
    }

    // ------------------------------------------------------------ talking to it

    public async Task<DeviceState> ReadAsync(CancellationToken ct = default)
    {
        var pilot = await Wiz.CallAsync(record.Address, "getPilot", port: port, ct: ct);
        string mac = Wiz.Text(pilot, "mac").ToLowerInvariant();
        if (mac.Length > 0 && record.HardwareId.Length > 0 && mac != record.HardwareId)
            throw new LedException($"Another WiZ device answers at {record.Address} now. Use Settings > Check connections to find this one.");
        return last = ToState(pilot);
    }

    public async Task<Applied> ApplyAsync(IReadOnlyDictionary<string, object> changes, CancellationToken ct = default)
    {
        var (pilot, values) = ToPilot(changes);
        var result = await Wiz.CallAsync(record.Address, "setPilot", pilot, port, ct);
        if (result["success"] is JsonValue v && v.TryGetValue<bool>(out var ok) && !ok) throw new LedException("The WiZ device refused the change.");
        last = last?.With(values);
        return new Applied(values);
    }

    public async Task<List<CheckStep>> CheckAsync(CancellationToken ct = default)
    {
        var steps = new List<CheckStep>();
        var ask = (targets ?? HomeNetwork.Broadcasts()).Concat(IPAddress.TryParse(record.Address, out var a) ? [a] : []);
        string? ip = (await Wiz.ScanAsync(ask, port: port, ct: ct)).FirstOrDefault(f => f.Value == record.HardwareId).Key;
        if (ip == null) steps.Add(new("Find it on your network", false, "It didn't answer. Check that it has power, and \"Allow local communication\" in the WiZ app's settings."));
        else if (ip != record.Address)
        {
            steps.Add(new("Find it on your network", true, $"Its address changed from {record.Address} to {ip}; updated."));
            record.Address = ip;
            SettingsChanged?.Invoke();
        }
        else steps.Add(new("Find it on your network", true, $"It answers at {ip}."));
        try
        {
            await ReadAsync(ct);
            steps.Add(new("Read its settings", true, "Working."));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            steps.Add(new("Read its settings", false, LedException.Friendly(e)));
        }
        return steps;
    }

    public void Reset() => last = null;
    public void Dispose() { }
}
