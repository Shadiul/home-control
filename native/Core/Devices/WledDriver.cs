using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HomeControl.Core;

/// <summary>
/// LED strips and lamps running WLED, over the home network: its own JSON API, and its realtime packets for music.
/// They need nothing from the user.
/// </summary>
/// <remarks>Protocol: kno.wled.ge, "JSON API" and "UDP Realtime".</remarks>
public sealed class WledDriver : IDeviceDriver
{
    public const string DriverId = "wled";
    public string Id => DriverId;
    public string Name => "WLED";
    public string Kind => Kinds.Light;
    public string About => "LED strips and lamps that run WLED";
    public string SearchTips =>
        "Check that the light has power and that its WLED page opens in a browser on this PC. If it does, enter its address yourself: some routers don't pass on the announcement a search listens for.";
    public bool Unproven => true;

    public async Task<IReadOnlyList<FoundDevice>> FindAsync(IReadOnlyList<DeviceRecord> known, CancellationToken ct = default)
    {
        var addresses = (await Mdns.FindAsync("_wled._tcp.local", ct: ct)).Select(a => a.ToString()).Concat(known.Select(k => k.Address)).Distinct();
        var found = await Task.WhenAll(addresses.Select(async ip =>
        {
            try
            {
                var info = await WledLight.GetAsync(ip, "info", ct);
                return new FoundDevice(DriverId, Kinds.Light, WledLight.MacOf(info), WledLight.NameOf(info), ip);
            }
            catch (LedException)
            {
                return null; // announced itself, but doesn't answer
            }
        }));
        return found.OfType<FoundDevice>().Where(f => f.HardwareId.Length > 0).DistinctBy(f => f.HardwareId).ToList();
    }

    /// <summary>There's no pairing: the first read finds out the rest.</summary>
    public Task<DeviceRecord> AddAsync(FoundDevice found, CancellationToken ct = default) => Task.FromResult(found.ToRecord());

    public IDeviceLink Connect(DeviceRecord device) => new WledLight(device);

    public IReadOnlyList<DetailField> Details { get; } =
    [
        new(DetailField.Address, "IP address", "The address of its WLED page") { Check = DetailField.CheckAddress },
    ];

    public string? AddByHand => Kinds.Light;
}

/// <summary>
/// The link to one WLED light. Changes go to the segments selected in WLED, as they do from its own app, and the
/// state shown is the main segment's.
/// </summary>
public sealed class WledLight : IDeviceLink, ILiveColour, IConnectionCheck
{
    /// <summary>WLED's names for what its LEDs can do: bits of "lc".</summary>
    const int Rgb = 1, White = 2, WarmCool = 4;
    const string Solid = "0";
    const int LedsPerPacket = 489;

    static readonly HttpClient Http = new(new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(3) }) { Timeout = TimeSpan.FromSeconds(6) };

    readonly DeviceRecord record;
    readonly object gate = new();
    IReadOnlyList<Feature> features;
    IReadOnlyList<Choice> effects = [];
    DeviceState? last;
    int can;
    bool kelvin;
    Socket? live;

    public event Action<DeviceState>? Reported { add { } remove { } } // it's polled
    public event Action? SettingsChanged;

    public WledLight(DeviceRecord record)
    {
        this.record = record;
        // What its LEDs can do is saved, so the screens know before the first read.
        can = int.TryParse(record.Get("capabilities"), NumberStyles.None, CultureInfo.InvariantCulture, out var saved) ? saved : Rgb;
        features = Build();
    }

    public IReadOnlyList<Feature> Features { get { lock (gate) return features; } }
    public string? Missing => record.Address.Length > 0 ? null : "Enter its IP address in its row in Settings.";
    public TimeSpan PollEvery => TimeSpan.FromSeconds(10);
    public bool ReadBack => false;

    List<Feature> Build()
    {
        var f = new List<Feature> { new ToggleFeature(Keys.Power, "Power") };
        if ((can & Rgb) != 0 && (can & White) != 0) f.Add(new ChoiceFeature(Keys.LightMode, "Light", [new("white", "White"), new("colour", "Colour")]));
        f.Add(new RangeFeature(Keys.Brightness, "Brightness", 1, 100, Unit: "%"));
        if ((can & WarmCool) != 0 && (can & White) != 0) f.Add(new RangeFeature(Keys.WhiteTemp, "Warmth", 0, 100));
        if ((can & Rgb) != 0) f.Add(new ColourFeature(Keys.Colour, "Colour"));
        if (effects.Count > 0)
        {
            f.Add(new ChoiceFeature(Keys.Effect, "Effect", effects) { Description = "WLED's own moving patterns" });
            f.Add(new RangeFeature(Keys.EffectSpeed, "Effect speed", 0, 100, Unit: "%"));
        }
        return f;
    }

    // ------------------------------------------------------------ its JSON API

    /// <summary>One of its "/json/..." pages.</summary>
    public static Task<JsonNode> GetNodeAsync(string ip, string page, CancellationToken ct) => SendAsync(ip, page, null, ct);

    public static async Task<JsonObject> GetAsync(string ip, string page, CancellationToken ct) =>
        await SendAsync(ip, page, null, ct) as JsonObject ?? throw new LedException("The device answered, but not like WLED does.");

    static async Task<JsonNode> SendAsync(string ip, string page, JsonObject? change, CancellationToken ct)
    {
        try
        {
            var url = new Uri($"http://{ip}/json/{page}");
            using var reply = change == null ? await Http.GetAsync(url, ct)
                : await Http.PostAsync(url, new StringContent(change.ToJsonString(), Encoding.UTF8, "application/json"), ct);
            if (!reply.IsSuccessStatusCode) throw new LedException($"The device at {ip} answered with an error ({(int)reply.StatusCode}). Is it running WLED?");
            return JsonNode.Parse(await reply.Content.ReadAsStringAsync(ct)) ?? throw new LedException("The device sent an empty answer.");
        }
        catch (Exception e) when (e is HttpRequestException or UriFormatException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new LedException($"Can't reach the WLED light at {ip}. Check that it has power and Wi-Fi.");
        }
        catch (JsonException)
        {
            throw new LedException($"The device at {ip} answered, but not like WLED does.");
        }
    }

    public static string MacOf(JsonObject info) => Wiz.Text(info, "mac").Replace(":", "").ToLowerInvariant();

    /// <summary>The name given to it in WLED. "WLED" is what every light is called until then.</summary>
    public static string NameOf(JsonObject info) => Wiz.Text(info, "name") is { Length: > 0 } n && n != "WLED" ? n : "WLED light";

    // ------------------------------------------------------------ its values and ours

    static int ToPercent(int value) => (int)Math.Round(value / 2.55);
    static int FromPercent(int percent) => (int)Math.Round(percent * 2.55);

    /// <summary>The segment whose state WLED itself shows: the main one, or the first.</summary>
    static JsonObject? MainSegment(JsonObject state)
    {
        if (state["seg"] is not JsonArray all) return null;
        int main = Wiz.Number(state, "mainseg") ?? 0;
        var segments = all.OfType<JsonObject>().ToList();
        return segments.FirstOrDefault(s => Wiz.Number(s, "id") == main) ?? segments.FirstOrDefault();
    }

    /// <summary>A "state" answer in the engine's terms.</summary>
    public DeviceState ToState(JsonObject state)
    {
        var d = new Dictionary<string, object>
        {
            [Keys.Power] = Wiz.Flag(state, "on"), [Keys.Brightness] = Math.Clamp(ToPercent(Wiz.Number(state, "bri") ?? 255), 1, 100),
        };
        var seg = MainSegment(state);
        var colours = (seg?["col"] as JsonArray)?.FirstOrDefault() as JsonArray;
        int Part(int i) => colours != null && i < colours.Count && colours[i] is JsonValue v && v.TryGetValue<int>(out var n) ? Math.Clamp(n, 0, 255) : 0;
        var (r, g, b, w) = (Part(0), Part(1), Part(2), Part(3));
        bool coloured = r + g + b > 0;
        var f = Features;
        if (f.Has(Keys.Colour))
        {
            var (h, s, _) = ColorMath.RgbToHsv((byte)r, (byte)g, (byte)b);
            d[Keys.Colour] = coloured ? new HueSat((int)Math.Round(h) % 360, (int)Math.Round(s * 100)) : last?.Colour(Keys.Colour) ?? new HueSat(30, 100);
        }
        if (f.Has(Keys.LightMode)) d[Keys.LightMode] = !coloured && w > 0 ? "white" : "colour";
        if (f.Has(Keys.WhiteTemp))
        {
            // Relative (0 warm to 255 cold), or in Kelvin when it's a large number.
            int cct = seg == null ? 127 : Wiz.Number(seg, "cct") ?? 127;
            kelvin = cct > 255;
            d[Keys.WhiteTemp] = Math.Clamp(kelvin ? (int)Math.Round((cct - 2700) / 38.0) : ToPercent(cct), 0, 100);
        }
        if (f.Has(Keys.Effect))
        {
            string fx = (seg == null ? 0 : Wiz.Number(seg, "fx") ?? 0).ToString(CultureInfo.InvariantCulture);
            d[Keys.Effect] = effects.Any(e => e.Value == fx) ? fx : Solid;
            d[Keys.EffectSpeed] = Math.Clamp(ToPercent(seg == null ? 128 : Wiz.Number(seg, "sx") ?? 128), 0, 100);
        }
        return new DeviceState(d);
    }

    /// <summary>The changes as a WLED state, and the values the light then has.</summary>
    public (JsonObject State, Dictionary<string, object> Values) ToChange(IReadOnlyDictionary<string, object> changes)
    {
        if (changes.TryGetValue(Keys.Power, out var on) && on is false) return (new JsonObject { ["on"] = false }, new() { [Keys.Power] = false });
        var values = new Dictionary<string, object>(changes) { [Keys.Power] = true };
        var state = new JsonObject { ["on"] = true };
        if (changes.TryGetValue(Keys.Brightness, out var b) && b is int level) state["bri"] = Math.Max(1, FromPercent(level));

        // "seg" without an ID means the selected segments, or the main one when none is selected.
        var seg = new JsonObject();
        var now = (last ?? new DeviceState(new Dictionary<string, object>())).With(changes);
        var f = Features;
        bool white = f.Has(Keys.Colour)
            ? f.Has(Keys.LightMode) && (changes.TryGetValue(Keys.LightMode, out var mode) ? mode is "white" : changes.ContainsKey(Keys.WhiteTemp) && !changes.ContainsKey(Keys.Colour))
            : (can & White) != 0;
        bool look = changes.Keys.Any(k => k is Keys.LightMode or Keys.WhiteTemp or Keys.Colour);
        if (look && white)
        {
            seg["col"] = new JsonArray(new JsonArray(0, 0, 0, 255));
            if (f.Has(Keys.WhiteTemp))
            {
                int warmth = now.Int(Keys.WhiteTemp) ?? 50;
                seg["cct"] = kelvin ? 2700 + warmth * 38 : FromPercent(warmth);
                values[Keys.WhiteTemp] = warmth;
            }
        }
        else if (look && f.Has(Keys.Colour))
        {
            var c = now.Colour(Keys.Colour) ?? new HueSat(30, 100);
            var (r, g, bl) = ColorMath.HsvToRgb(c.H, c.S / 100.0, 1);
            seg["col"] = new JsonArray((can & White) != 0 ? new JsonArray((int)r, (int)g, (int)bl, 0) : new JsonArray((int)r, (int)g, (int)bl));
            values[Keys.Colour] = c;
        }
        if (look && f.Has(Keys.LightMode)) values[Keys.LightMode] = white ? "white" : "colour";

        if (f.Has(Keys.Effect))
        {
            // Picking a colour shows that colour; an effect picked afterwards uses it.
            string? fx = changes.TryGetValue(Keys.Effect, out var e) ? e as string : look ? Solid : null;
            if (fx != null && int.TryParse(fx, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            {
                seg["fx"] = id;
                values[Keys.Effect] = fx;
            }
            if (changes.TryGetValue(Keys.EffectSpeed, out var s) && s is int speed) seg["sx"] = FromPercent(speed);
        }
        if (seg.Count > 0) state["seg"] = seg;
        return (state, values);
    }

    /// <summary>What the light can do and is called, from its "info" page and its list of effects.</summary>
    public void Learn(JsonObject info, JsonArray? effectNames)
    {
        var leds = info["leds"] as JsonObject;
        // The main segment's LEDs, when it says so per segment. Firmware from before 0.13 only has "rgbw".
        int lc = leds == null ? Rgb : Wiz.Number(leds, "lc") ?? (Wiz.Flag(leds, "rgbw") ? Rgb | White : Rgb);
        if (leds?["seglc"] is JsonArray { Count: > 0 } each && each[0] is JsonValue v && v.TryGetValue<int>(out var first) && (first & 7) != 0) lc = first;
        lc &= Rgb | White | WarmCool;
        if ((lc & (Rgb | White)) == 0) lc = Rgb;
        lock (gate)
        {
            can = lc;
            if (effectNames != null)
                effects = effectNames.Select((n, i) => new Choice(i.ToString(CultureInfo.InvariantCulture), n is JsonValue t && t.TryGetValue<string>(out var s) ? s : "-"))
                                     .Where(c => c.Name is not ("RSVD" or "-")).ToList();
            var built = Build();
            if (!Same(built, features)) features = built;
        }

        bool changed = false;
        void Save(string key, string value)
        {
            if (record.Get(key) == value) return;
            record.Set(key, value);
            changed = true;
        }
        Save("capabilities", lc.ToString(CultureInfo.InvariantCulture));
        Save("leds", ((leds == null ? null : Wiz.Number(leds, "count")) ?? 1).ToString(CultureInfo.InvariantCulture));
        Save("udp_port", (Wiz.Number(info, "udpport") ?? 21324).ToString(CultureInfo.InvariantCulture));
        // Added by its address alone: now its ID and name are known.
        if (record.HardwareId.Length == 0 && MacOf(info) is { Length: > 0 } mac) (record.HardwareId, changed) = (mac, true);
        if (record.Name.Length == 0) (record.Name, changed) = (NameOf(info), true);
        if (changed) SettingsChanged?.Invoke();
    }

    static bool Same(IReadOnlyList<Feature> a, IReadOnlyList<Feature> b) => a.Count == b.Count && a.Zip(b).All(p => p.First.Key == p.Second.Key
        && ((p.First as ChoiceFeature)?.Options ?? []).SequenceEqual((p.Second as ChoiceFeature)?.Options ?? []));

    // ------------------------------------------------------------ talking to it

    public async Task<DeviceState> ReadAsync(CancellationToken ct = default)
    {
        if (last == null)
        {
            var info = await GetAsync(record.Address, "info", ct);
            if (record.HardwareId.Length > 0 && MacOf(info) is { Length: > 0 } mac && mac != record.HardwareId)
                throw new LedException($"Another WLED light answers at {record.Address} now. Use Settings > Check connections to find this one.");
            Learn(info, await GetNodeAsync(record.Address, "eff", ct) as JsonArray);
        }
        return last = ToState(await GetAsync(record.Address, "state", ct));
    }

    public async Task<Applied> ApplyAsync(IReadOnlyDictionary<string, object> changes, CancellationToken ct = default)
    {
        var (state, values) = ToChange(changes);
        await SendAsync(record.Address, "state", state, ct);
        last = last?.With(values);
        return new Applied(values);
    }

    public async Task<List<CheckStep>> CheckAsync(CancellationToken ct = default)
    {
        var steps = new List<CheckStep>();
        string? ip = null;
        foreach (var address in (await Mdns.FindAsync("_wled._tcp.local", ct: ct)).Select(a => a.ToString()).Prepend(record.Address).Distinct())
        {
            try
            {
                string mac = MacOf(await GetAsync(address, "info", ct));
                if (mac != record.HardwareId && record.HardwareId.Length > 0) continue;
                ip = address;
                break;
            }
            catch (LedException)
            {
                // not there: try the next
            }
        }
        if (ip == null) steps.Add(new("Find it on your network", false, "It didn't answer. Check that it has power and Wi-Fi. If its address changed, enter the new one in its row."));
        else if (ip != record.Address)
        {
            steps.Add(new("Find it on your network", true, $"Its address changed from {record.Address} to {ip}; updated."));
            record.Address = ip;
            SettingsChanged?.Invoke();
        }
        else steps.Add(new("Find it on your network", true, $"It answers at {ip}."));
        if (ip == null) return steps;
        try
        {
            last = null;
            await ReadAsync(ct);
            steps.Add(new("Read its settings", true, "Working."));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            steps.Add(new("Read its settings", false, LedException.Friendly(e)));
        }
        return steps;
    }

    // ------------------------------------------------------------ music

    int Saved(string key, int usual) => int.TryParse(record.Get(key), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : usual;

    public async Task LiveBeginAsync(CancellationToken ct = default)
    {
        await SendAsync(record.Address, "state", new JsonObject { ["on"] = true }, ct);
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        s.Connect(IPAddress.Parse(record.Address.Split(':')[0]), Saved("udp_port", 21324));
        Interlocked.Exchange(ref live, s)?.Dispose();
    }

    /// <summary>One colour on every LED. WLED goes back to what it showed 2 seconds after the last packet.</summary>
    public void LiveSend(double h, double s, double v)
    {
        var socket = live ?? throw new LedException("Lost the connection to the light.");
        foreach (var packet in Packets(ColorMath.HsvToRgb(h, s, Math.Clamp(v, 0, 1)), Saved("leds", 1))) socket.Send(packet);
    }

    /// <summary>"DNRGB" packets: protocol 4, seconds to hold, the first LED, then three bytes for each.</summary>
    public static IEnumerable<byte[]> Packets((byte R, byte G, byte B) colour, int leds)
    {
        leds = Math.Clamp(leds, 1, 2048);
        for (int start = 0; start < leds; start += LedsPerPacket)
        {
            int n = Math.Min(LedsPerPacket, leds - start);
            var p = new byte[4 + n * 3];
            (p[0], p[1], p[2], p[3]) = (4, 2, (byte)(start >> 8), (byte)start);
            for (int i = 0; i < n; i++) (p[4 + i * 3], p[5 + i * 3], p[6 + i * 3]) = (colour.R, colour.G, colour.B);
            yield return p;
        }
    }

    public void Reset()
    {
        last = null;
        Interlocked.Exchange(ref live, null)?.Dispose();
    }

    public void Dispose() => Reset();
}
